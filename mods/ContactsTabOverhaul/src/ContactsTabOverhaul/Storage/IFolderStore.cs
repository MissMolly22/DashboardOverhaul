namespace ContactsTabOverhaul.Storage;

// Where folder data lives. The rest of the mod only talks to this interface, so a cloud-synced store can be added
// later without touching the model or the UI.
public interface IFolderStore
{
    // Returns the saved data for this account, or empty data if there is none. Never throws for missing/bad data.
    FolderData Load(string ownerId);

    // Saves a snapshot. May write in the background; the latest call always wins.
    void Save(string ownerId, FolderData data);
}
