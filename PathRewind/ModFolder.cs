using MegaCrit.Sts2.Core.Modding;

namespace PathRewind;

/// <summary>
/// This mod's own storage folder, provided by the game's ModStorage API
/// (<c>MegaCrit.Sts2.Core.Modding.ModStorage</c>, available since game v0.115.0).
///
/// Megacrit's Workshop rules (rule 5, "No Global Filesystem Access") require mods to keep their
/// data in the dedicated per-mod storage location instead of the shared filesystem, so snapshots
/// live inside this mod's own folder and never touch the player's other files or the game saves.
/// </summary>
internal sealed class ModFolder
{
    private readonly ModStorage _storage;

    private ModFolder(ModStorage storage)
    {
        _storage = storage;
    }

    public static ModFolder For(string modId)
    {
        return new ModFolder(ModStorage.For(modId));
    }

    public bool CreateFolder(string relative)
    {
        return _storage.CreateFolder(relative);
    }

    public bool WriteText(string relative, string text)
    {
        return _storage.WriteText(relative, text);
    }

    public string ReadText(string relative)
    {
        return _storage.ReadText(relative);
    }

    public bool Exists(string relative)
    {
        return _storage.Exists(relative);
    }

    public void Delete(string relative)
    {
        _storage.Delete(relative);
    }
}