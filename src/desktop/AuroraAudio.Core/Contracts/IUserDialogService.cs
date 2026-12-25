namespace AuroraAudio.Core.Contracts;

/// <summary>UI dialogs abstracted so view models stay testable and free of WPF references.</summary>
public interface IUserDialogService
{
    bool Confirm(string title, string message);
    void Alert(string title, string message);
    string? PromptText(string title, string prompt, string initialValue = "", string? hint = null);
    string? PromptSavePreset(string title, string initialName, out string category, out string description);
    string? OpenJsonFile();
    string? SaveJsonFile(string suggestedName);
    string? SaveTextFile(string suggestedName, string filter);
    void OpenFolder(string path);
}
