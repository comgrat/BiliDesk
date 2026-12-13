using BiliDesk.Models;

namespace BiliDesk.Services;

// The private child-process pipe terminates in the Electron main process.
// Only the main process has access to the desktop secret service.
public sealed class CredentialStore(Action<BiliSession> save)
{
    public void SaveSession(BiliSession session) => save(session);
}
