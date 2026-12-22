using Mutagen.Bethesda.Plugins;
using Noggog;

namespace Mutagen.Bethesda.Archives.DI;

public interface ICheckArchiveApplicability
{
    /// <summary>
    /// Analyzes whether an Archive would typically apply to a given ModKey. <br />
    ///  <br />
    /// - Is extension of the proper type <br />
    /// - Does the name match <br />
    /// - Does the name match, with an extra ` - AssetType` suffix considered
    /// </summary>
    /// <param name="modKey">ModKey to check applicability for</param>
    /// <param name="archiveFileName">Filename of the Archive, with extension</param>
    /// <returns>True if Archive is typically applicable to the given ModKey</returns>
    bool IsApplicable(ModKey modKey, FileName archiveFileName);
}

public sealed class CheckArchiveApplicability : ICheckArchiveApplicability
{
    private readonly IArchiveExtensionProvider _archiveExtensionProvider;

    public CheckArchiveApplicability(IArchiveExtensionProvider archiveExtensionProvider)
    {
        _archiveExtensionProvider = archiveExtensionProvider;
    }

    /// <inheritdoc />
    public bool IsApplicable(ModKey modKey, FileName archiveFileName)
    {
        if (!archiveFileName.Extension.Equals(_archiveExtensionProvider.Get(), StringComparison.OrdinalIgnoreCase)) return false;
        var archive = archiveFileName.NameWithoutExtension.AsSpan();
        var plugin = modKey.Name.AsSpan();
        if (IsNamedAfter(plugin, archive)) return true;

        // Starfield's plugin of a plugin's blueprint ships has no archives of its own: the texts of BlueprintShips-SFBGS050.esm
        // are in "SFBGS050 - Main.ba2"
        return PluginOfBlueprintShips(modKey) is { } owner && IsNamedAfter(owner, archive);
    }

    private const string BlueprintShipsPrefix = "BlueprintShips-";

    /// <summary>The name of the plugin whose blueprint ships this one holds; null when it is no such plugin</summary>
    internal static string? PluginOfBlueprintShips(ModKey modKey) =>
        modKey.Name.StartsWith(BlueprintShipsPrefix, StringComparison.OrdinalIgnoreCase)
            ? modKey.Name.Substring(BlueprintShipsPrefix.Length)
            : null;

    private static bool IsNamedAfter(ReadOnlySpan<char> plugin, ReadOnlySpan<char> archive)
    {
        // See if the name matches straight up
        if (plugin.Equals(archive, StringComparison.OrdinalIgnoreCase)) return true;

        // Trim ending "type" information and try again
        var delimIndex = archive.LastIndexOf(" - ");
        if (delimIndex == -1) return false;

        return plugin.Equals(archive.Slice(0, delimIndex), StringComparison.OrdinalIgnoreCase);
    }
}