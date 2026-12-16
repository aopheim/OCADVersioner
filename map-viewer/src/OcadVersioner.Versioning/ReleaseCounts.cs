using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcadVersioner.Versioning;

/// <summary>
/// The version list's +N and −N for a release: the symbol filter's totals for
/// the release against the one below it, kept in the release's metadata.
/// </summary>
/// <remarks>
/// A new release is counted as it is made. Older ones - counted by the Angular
/// app, which matched objects by id and counted edits apart, or by nobody - are
/// counted again whenever their pair is on screen anyway, so filling them in
/// never loads a map of its own.
/// </remarks>
public static class ReleaseCounts
{
    /// <summary>The marker for counts worked out the symbol filter's way.</summary>
    public const int CurrentVersion = 1;

    /// <summary>
    /// The release whose counts the pair on screen can fill in, or null.
    /// </summary>
    /// <remarks>
    /// Only a release against the one directly below it - the pair a click in the
    /// list shows - or the oldest release shown against itself, which has nothing
    /// before it. A row counted this way already is left alone.
    /// </remarks>
    public static ProjectVersion ToRecount(IReadOnlyList<ProjectVersion> versions, string newer, string older)
    {
        if (!VersionNaming.TryParse(newer, out int number))
            return null;

        ProjectVersion release = versions?.FirstOrDefault(v => v.Number == number);
        if (release is null || release.Metadata.SymbolCountsVersion == CurrentVersion)
            return null;

        return ProjectFolder.Comparison(number, versions).Older == older ? release : null;
    }

    /// <summary>
    /// Metadata as it was, with the counts set and marked as the filter's.
    /// </summary>
    /// <param name="metadataJson">The file as read, or null when there is none.</param>
    /// <param name="versionNumber">Written into a file made from nothing.</param>
    /// <returns>
    /// The text to write, or null when the file is there but is not a JSON
    /// object: somebody may want to repair it by hand.
    /// </returns>
    /// <remarks>
    /// Edited as JSON rather than read into <see cref="VersionMetadata"/> and
    /// written out again, so every other field - and the way the browser wrote
    /// it - is left exactly as it was.
    /// </remarks>
    public static string Rewrite(string metadataJson, int added, int removed, int versionNumber = 0)
    {
        JsonObject metadata;
        if (metadataJson is null) {
            metadata = new JsonObject { ["versionNumber"] = versionNumber };
        }
        else {
            try {
                metadata = JsonNode.Parse(metadataJson) as JsonObject;
            }
            catch (JsonException) {
                return null;
            }

            if (metadata is null)
                return null;
        }

        metadata["numberOfAddedSymbols"] = added;
        metadata["numberOfEditedSymbols"] = 0;
        metadata["numberOfDeletedSymbols"] = removed;
        metadata["symbolCountsVersion"] = CurrentVersion;

        return metadata.ToJsonString();
    }
}
