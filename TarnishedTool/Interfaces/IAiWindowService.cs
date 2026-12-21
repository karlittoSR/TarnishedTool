// 

using TarnishedTool.ViewModels;

namespace TarnishedTool.Interfaces;

public interface IAiWindowService
{
    /// <param name="activate">false when it opens on its own (a target being locked on), so it
    /// does not take the focus from the game.</param>
    void OpenAiWindow(ChrInsEntry entry, bool activate = true);
    bool HasAiWindow(nint chrIns);
    void UpdateAiWindow(nint oldChrIns, ChrInsEntry newEntry);
    void CloseAllAiWindows();
    void CloseSpecificWindow(nint chrIns);
}