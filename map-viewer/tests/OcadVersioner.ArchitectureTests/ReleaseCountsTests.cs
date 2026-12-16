using System.Text.Json;
using System.Text.Json.Nodes;

using NUnit.Framework;

using OcadVersioner.Versioning;

namespace OcadVersioner.ArchitectureTests;

/// <summary>
/// The version list's +N and −N for a release are the symbol filter's totals for
/// that release against the one below it. They are stored in the release's
/// metadata, and filled in for older releases whenever that pair is on screen.
/// </summary>
[TestFixture]
public sealed class ReleaseCountsTests
{
    /* -------------------------------------------- which row the screen can fill */

    [Test]
    public void AReleaseShownAgainstTheOneBelowItIsRecounted()
    {
        var versions = Releases(1, 2, 3);

        Assert.That(ReleaseCounts.ToRecount(versions, "V3", "V2")?.Name, Is.EqualTo("V3"));
    }

    [Test]
    public void TheOldestReleaseShownAgainstItselfIsRecounted()
    {
        var versions = Releases(1, 2, 3);

        Assert.That(ReleaseCounts.ToRecount(versions, "V1", "V1")?.Name, Is.EqualTo("V1"),
            "With nothing before it the oldest release is shown against itself, and counts as all new.");
    }

    [Test]
    public void TheOneBelowIsWhateverIsActuallyThere()
    {
        var versions = Releases(1, 4);

        Assert.That(ReleaseCounts.ToRecount(versions, "V4", "V1")?.Name, Is.EqualTo("V4"));
    }

    [TestCase("V3", "V1", Description = "a hand-picked pair skipping a release")]
    [TestCase("V2", "V2", Description = "a release that is not the oldest, against itself")]
    [TestCase("current", "V3", Description = "the working file is not a release")]
    [TestCase("current", "current", Description = "no releases at all")]
    public void AnyOtherPairIsNoRowsNumbers(string newer, string older)
    {
        var versions = Releases(1, 2, 3);

        Assert.That(ReleaseCounts.ToRecount(versions, newer, older), Is.Null);
    }

    [Test]
    public void ARowAlreadyCountedThisWayIsLeftAlone()
    {
        var versions = Releases(1, 2, 3);
        versions[2].Metadata.SymbolCountsVersion = ReleaseCounts.CurrentVersion;

        Assert.That(ReleaseCounts.ToRecount(versions, "V3", "V2"), Is.Null);
    }

    [Test]
    public void ARowCountedByTheAngularAppIsCountedAgain()
    {
        var versions = Releases(1, 2, 3);
        versions[2].Metadata.NumberOfAddedSymbols = 696;
        versions[2].Metadata.NumberOfEditedSymbols = 284;

        Assert.That(ReleaseCounts.ToRecount(versions, "V3", "V2")?.Name, Is.EqualTo("V3"),
            "Angular matched objects by id and counted edits apart, so its numbers never match the filter's.");
    }

    [Test]
    public void AReleaseNoLongerInTheFolderIsNotCounted()
        => Assert.That(ReleaseCounts.ToRecount(Releases(1, 2), "V3", "V2"), Is.Null);

    /* ------------------------------------------------------ writing them down */

    [Test]
    public void RewritingSetsTheCountsAndTheMarker()
    {
        const string json = """
            {
              "title": "Rydda stiar",
              "versionCreatedAt": "2026-09-09T08:30:00.000Z",
              "versionNumber": 4,
              "numberOfAddedSymbols": 696,
              "numberOfEditedSymbols": 284,
              "numberOfDeletedSymbols": 669
            }
            """;

        VersionMetadata read = Read(ReleaseCounts.Rewrite(json, added: 120, removed: 37));

        Assert.Multiple(() => {
            Assert.That(read.NumberOfAddedSymbols, Is.EqualTo(120));
            Assert.That(read.NumberOfDeletedSymbols, Is.EqualTo(37));
            Assert.That(read.NumberOfEditedSymbols, Is.EqualTo(0),
                "The filter counts an edit as one removed and one added; nothing is left to call edited.");
            Assert.That(read.SymbolCountsVersion, Is.EqualTo(ReleaseCounts.CurrentVersion));
        });
    }

    [Test]
    public void RewritingKeepsEverythingElseAsItWas()
    {
        const string json = """
            {"title":"Rydda stiar","description":"Etter befaring","versionCreatedAt":"2026-09-09T08:30:00.000Z","versionNumber":4,"numberOfAddedSymbols":1,"numberOfEditedSymbols":2,"numberOfDeletedSymbols":3,"somethingAngularAdds":{"x":1}}
            """;

        JsonObject rewritten = JsonNode.Parse(ReleaseCounts.Rewrite(json, 5, 6)).AsObject();

        Assert.Multiple(() => {
            Assert.That((string)rewritten["title"], Is.EqualTo("Rydda stiar"));
            Assert.That((string)rewritten["description"], Is.EqualTo("Etter befaring"));
            Assert.That((string)rewritten["versionCreatedAt"], Is.EqualTo("2026-09-09T08:30:00.000Z"),
                "Written back as the browser wrote it, not re-formatted by .NET.");
            Assert.That((int)rewritten["versionNumber"], Is.EqualTo(4));
            Assert.That((int)rewritten["somethingAngularAdds"]["x"], Is.EqualTo(1),
                "A field this app does not know is somebody else's, and stays.");
        });
    }

    [Test]
    public void AMissingMetadataFileIsWrittenFresh()
    {
        VersionMetadata read = Read(ReleaseCounts.Rewrite(null, 5, 6, versionNumber: 3));

        Assert.Multiple(() => {
            Assert.That(read.VersionNumber, Is.EqualTo(3));
            Assert.That(read.NumberOfAddedSymbols, Is.EqualTo(5));
            Assert.That(read.SymbolCountsVersion, Is.EqualTo(ReleaseCounts.CurrentVersion));
        });
    }

    [TestCase("{ not json")]
    [TestCase("[1, 2]")]
    public void ABrokenMetadataFileIsNotOverwritten(string json)
        => Assert.That(ReleaseCounts.Rewrite(json, 5, 6), Is.Null,
            "Somebody may want to repair it by hand; counts are not worth losing their text over.");

    [Test]
    public void TheMarkerIsReadBackFromDisk()
    {
        VersionMetadata metadata = ProjectFolder
            .ReleasesIn([new ReleaseFolder("V2", true, ReleaseCounts.Rewrite("""{"versionNumber":2}""", 1, 1))])
            .Single()
            .Metadata;

        Assert.That(metadata.SymbolCountsVersion, Is.EqualTo(ReleaseCounts.CurrentVersion));
    }

    [Test]
    public void AngularMetadataHasNoMarker()
    {
        var metadata = new VersionMetadata { VersionNumber = 1 };

        Assert.That(JsonSerializer.Serialize(metadata, AngularJson.Options), Does.Not.Contain("symbolCountsVersion"),
            "Left out when unset, so files this app never counted look exactly as before.");
    }

    private static VersionMetadata Read(string json)
        => JsonSerializer.Deserialize<VersionMetadata>(json, AngularJson.Options);

    private static IReadOnlyList<ProjectVersion> Releases(params int[] numbers)
        => ProjectFolder.ReleasesIn(
            numbers.Select(n => new ReleaseFolder(VersionNaming.NameFor(n), true, null)));
}
