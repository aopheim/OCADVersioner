using System.Text;

using NUnit.Framework;

using OcadVersioner.Core;
using OcadVersioner.Ocd;

using static OcadVersioner.Core.Tests.SymbolChangesTests;

namespace OcadVersioner.Core.Tests;

/// <summary>
/// What the file properties table says about two versions. Objects and symbols
/// come from the merge fixtures; georeferences, background maps and print
/// settings, which those lack, are written into a copy of base.ocd.
/// </summary>
[TestFixture]
public sealed class FilePropertiesTests
{
    private const string Utm32 = "\tm15000\ta0.00\tr1\tx625000\ty6764000\td250.00\ti63005\te25832";

    [Test]
    public void AFileComparedWithItselfListsEveryPropertyOnceAndChangesNone()
    {
        IReadOnlyList<FileProperty> properties = Compare(Base(), Base());

        Assert.Multiple(() => {
            Assert.That(properties.Select(p => p.Id), Is.EquivalentTo(Enum.GetValues<FilePropertyId>()).And.Unique);
            Assert.That(Changed(properties), Is.Empty);
            Assert.That(properties.SelectMany(p => p.Notes), Is.Empty);
        });
    }

    [Test]
    public void PropertiesOfOneGroupStandTogether()
        => Assert.That(FileProperties.Rows(Compare(Base(), Base()), changedOnly: false).Count(r => r.StartsGroup),
                       Is.EqualTo(Enum.GetValues<FilePropertyGroup>().Length));

    [Test]
    public void ValuesAreReadFromTheFile()
    {
        IReadOnlyList<FileProperty> properties = Compare(Base(), Base());
        string Value(FilePropertyId id) => properties.Single(p => p.Id == id).Newer;

        Assert.Multiple(() => {
            Assert.That(Value(FilePropertyId.Scale), Is.EqualTo("1:10\u00A0000"));
            Assert.That(Value(FilePropertyId.Rotation), Is.EqualTo("0°"));
            Assert.That(Value(FilePropertyId.GridDistance), Is.EqualTo("250 m"));
            Assert.That(Value(FilePropertyId.Symbols), Is.EqualTo("203"));
            Assert.That(Value(FilePropertyId.SymbolsInUse), Is.EqualTo("7"));
            Assert.That(Value(FilePropertyId.Colours), Is.EqualTo("40"));
            Assert.That(Value(FilePropertyId.Objects), Is.EqualTo("8"));
            Assert.That(Value(FilePropertyId.Points), Is.EqualTo("3"));
            Assert.That(Value(FilePropertyId.Lines), Is.EqualTo("2"));
            Assert.That(Value(FilePropertyId.Areas), Is.EqualTo("3"));
            Assert.That(Value(FilePropertyId.Texts), Is.EqualTo("0"));
            Assert.That(Value(FilePropertyId.BackgroundMaps), Is.EqualTo("0"));
            Assert.That(Value(FilePropertyId.FileFormat), Is.EqualTo("OCAD 2018"));
            Assert.That(Value(FilePropertyId.OcadBuild), Is.EqualTo("8.6"));
        });
    }

    [Test]
    public void AMapWithoutRealWorldCoordinatesHasNoCoordinateSystemOrOrigin()
    {
        IReadOnlyList<FileProperty> properties = Compare(Base(), Base());

        Assert.That(properties.Where(p => p.Newer is null).Select(p => p.Id),
                    Is.SupersetOf(new[] { FilePropertyId.CoordinateSystem, FilePropertyId.MapOrigin }));
    }

    [Test]
    public void TheGeoreferenceIsComparedPartByPart()
        => Assert.That(Changed(Compare(
                Replacing(SettingType.Scale, Utm32),
                Replacing(SettingType.Scale, "\tm10000\ta2.40\tr1\tx626000.5\ty6764000\td250.00\ti63006\te25833"))),
            Is.EqualTo(new[] {
                "Scale 1:15 000 > 1:10 000",
                "Rotation 0° > 2.4°",
                "CoordinateSystem UTM 32N (EPSG:25832) > UTM 33N (EPSG:25833)",
                "MapOrigin 625 000, 6 764 000 > 626 000.5, 6 764 000",
            }));

    [TestCase("\tm15000\tr1\tx0\ty0\ti63005", "UTM 32N")]
    [TestCase("\tm15000\tr1\tx0\ty0\ti-2032", "UTM 32S")]
    [TestCase("\tm15000\tr1\tx0\ty0\ti0\te3006", "EPSG:3006")]
    [TestCase("\tm15000\tr1\tx0\ty0\ti999999", "OCAD 999999")]
    [TestCase("\tm15000\tr0\tx0\ty0\ti63005", null)]
    public void CoordinateSystemsAreNamed(string scale, string expected)
    {
        OcadFile file = Replacing(SettingType.Scale, scale);

        Assert.That(Compare(file, file).Single(p => p.Id == FilePropertyId.CoordinateSystem).Newer, Is.EqualTo(expected));
    }

    [Test]
    public void AChangeTooSmallToReadIsStillAChange()
        => Assert.That(Changed(Compare(
                Replacing(SettingType.Scale, Utm32),
                Replacing(SettingType.Scale, Utm32.Replace("a0.00", "a0.001")))),
            Is.EqualTo(new[] { "Rotation 0° > 0° (Other)" }));

    [Test]
    public void ObjectCountsFollowWhatWasDrawn()
        => Assert.That(Changed(Compare(Read("base"), Read("kari"))).Where(c => c.StartsWith("Objects") || c.StartsWith("Points") || c.StartsWith("Lines")),
                       Is.EqualTo(new[] { "Objects 8 > 9", "Points 3 > 2", "Lines 2 > 4" }));

    [Test]
    public void AnEditedSymbolIsNotedWhenTheCountStaysTheSame()
        => Assert.That(Changed(Compare(Read("base"), Read("kari"))), Does.Contain("Symbols 203 > 203 (1 Edited)"));

    [Test]
    public void ARenamedColourAndADuplicatedSymbolAreFound()
        => Assert.That(Changed(Compare(Read("base"), Read("kari_settings"))), Is.EqualTo(new[] {
            "Symbols 203 > 204",
            "Colours 40 > 40 (1 Edited)",
        }));

    [Test]
    public void SavingInAnotherFormatDoesNotEditEverySymbol()
        => Assert.That(Changed(Compare(Read("base_v11"), Read("base"))),
                       Has.None.StartsWith("Symbols ").And.Contains("FileFormat OCAD 11 > OCAD 2018"));

    [Test]
    public void ReorderedColoursAreAChange()
    {
        // Colours print in list order.
        OcadFile older = Adding((SettingType.Color, "One\tn901"), (SettingType.Color, "Two\tn902"));
        OcadFile newer = Adding((SettingType.Color, "Two\tn902"), (SettingType.Color, "One\tn901"));

        Assert.That(Changed(Compare(older, newer)), Is.EqualTo(new[] { "Colours 42 > 42 (Reordered)" }));
    }

    [Test]
    public void MovedBackgroundMapsAreTellableFromReplacedOnes()
    {
        OcadFile older = Adding((SettingType.Template, @"C:\maps\photo.jpg" + "\ts1\tx10\ty10"),
                                (SettingType.Template, "lidar.tif\ts1\tx0\ty0\td0"),
                                (SettingType.Template, "old.tif\ts1\tx0\ty0"));
        OcadFile newer = Adding((SettingType.Template, @"D:\photo.jpg" + "\ts1\tx12\ty10"),
                                (SettingType.Template, "lidar.tif\ts1\tx0\ty0\td50"),
                                (SettingType.Template, "new.tif\ts1\tx0\ty0"));

        Assert.That(Changed(Compare(older, newer)),
                    Is.EqualTo(new[] { "BackgroundMaps 3 > 3 (1 Added, 1 Removed, 1 Moved, 1 Edited)" }));
    }

    [Test]
    public void ShowingOrHidingABackgroundMapIsNotAChange()
        => Assert.That(Changed(Compare(Adding((SettingType.Template, "photo.jpg\ts1\tx10")),
                                       Adding((SettingType.Template, "photo.jpg\ts0\tx10")))), Is.Empty);

    [Test]
    public void TheSameBackgroundMapTwiceIsTwoMaps()
        => Assert.That(Changed(Compare(Adding((SettingType.Template, "photo.jpg\tx1")),
                                       Adding((SettingType.Template, "photo.jpg\tx1"), (SettingType.Template, "photo.jpg\tx2")))),
                       Is.EqualTo(new[] { "BackgroundMaps 1 > 2" }));

    [Test]
    public void PrintSettingsAreComparedInMillimetres()
        => Assert.That(Changed(Compare(Adding((SettingType.Print, "\ta10000\tL-70\tB-99\tR70\tT99")),
                                       Adding((SettingType.Print, "\ta7500\tL-60\tB-99\tR80\tT99")))),
                       Is.EqualTo(new[] {
                           "PrintScale 1:10 000 > 1:7 500",
                           "PrintArea 140 × 198 mm > 140 × 198 mm (Shifted)",
                       }));

    [Test]
    public void OnlyChangedRowsStillStartTheirGroups()
    {
        IReadOnlyList<FilePropertyRow> rows = FileProperties.Rows(Compare(Read("base"), Read("kari")), changedOnly: true);

        Assert.Multiple(() => {
            Assert.That(rows.Select(r => r.Property.Changed), Has.All.True);
            Assert.That(rows.Where(r => r.StartsGroup).Select(r => r.Property.Group),
                        Is.EqualTo(rows.Select(r => r.Property.Group).Distinct()));
        });
    }

    [Test]
    public void TheStoreAnswersForMapsItHoldsAndNoOthers()
    {
        using var store = new MapStore();
        store.Load("base", "base.ocd", Fixture("base.ocd"));

        Assert.Multiple(() => {
            Assert.That(store.FileProperties("base", "base"), Is.Not.Empty);
            Assert.That(store.FileProperties("base", "nowhere"), Is.Null);
        });
    }

    private static IReadOnlyList<FileProperty> Compare(OcadFile older, OcadFile newer) => FileProperties.Between(older, newer);

    /// <summary>The changed properties, as "Id older > newer (notes)".</summary>
    private static string[] Changed(IReadOnlyList<FileProperty> properties)
        => [.. properties.Where(p => p.Changed).Select(p =>
            $"{p.Id} {p.Older} > {p.Newer}".Replace('\u00A0', ' ')
            + (p.Notes.Count == 0 ? "" : $" ({string.Join(", ", p.Notes.Select(n => n.Count == 0 ? $"{n.Kind}" : $"{n.Count} {n.Kind}"))})"))];

    private static OcadFile Read(string name) => OcadFile.Read(Fixture(name + ".ocd"));

    private static OcadFile Base() => Read("base");

    /// <summary>base.ocd with more parameter strings.</summary>
    private static OcadFile Adding(params (int Type, string Text)[] settings)
        => settings.Aggregate(Base(), (file, s) => Written(file, s.Type, s.Text, over: 0));

    /// <summary>base.ocd with its string of this type rewritten.</summary>
    private static OcadFile Replacing(int type, string text) => Written(Base(), type, text, over: type);

    /// <summary>
    /// The file with a string appended and an index entry pointed at it: the first
    /// whose type is <paramref name="over"/>, where 0 is a free one.
    /// </summary>
    private static OcadFile Written(OcadFile file, int type, string text, int over)
    {
        byte[] content = [.. Encoding.Latin1.GetBytes(text), 0];
        byte[] bytes = [.. new OcadEditor(file).ToArray(), .. content];

        // A block is a pointer to the next one and 256 entries of position,
        // length, type and object.
        for (int block = BitConverter.ToInt32(bytes, 32); block != 0; block = BitConverter.ToInt32(bytes, block)) {
            for (int entry = block + 4; entry < block + 4 + 256 * 16; entry += 16) {
                if (BitConverter.ToInt32(bytes, entry + 8) != over)
                    continue;

                int[] fields = [bytes.Length - content.Length, content.Length, type, 0];
                Buffer.BlockCopy(fields, 0, bytes, entry, 16);
                return OcadFile.Read(bytes);
            }
        }

        throw new InvalidOperationException($"No index entry of type {over}.");
    }
}
