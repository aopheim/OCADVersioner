using System.Text.Json;
using System.Text.RegularExpressions;

using NUnit.Framework;

namespace OcadVersioner.ArchitectureTests;

/// <summary>
/// Every key has text in every language, so none shows up as a raw <c>#_key</c>
/// on someone's screen.
/// </summary>
[TestFixture]
public sealed class TranslationTests
{
    private static string BlazorFolder
        => Path.Combine(Repo.Src, "OcadVersioner.Web", "wwwroot", "i18n");

    [Test]
    public void BothLanguagesHaveTheSameKeys()
    {
        Dictionary<string, string> en = Read(Path.Combine(BlazorFolder, "en.json"));
        Dictionary<string, string> no = Read(Path.Combine(BlazorFolder, "no.json"));

        Assert.Multiple(() => {
            Assert.That(en.Keys.Except(no.Keys), Is.Empty, "English keys with no Norwegian text.");
            Assert.That(no.Keys.Except(en.Keys), Is.Empty, "Norwegian keys with no English text.");
        });
    }

    /// <summary>
    /// The file properties dialog builds these keys from enum names, so a new name
    /// in Core needs text that no compiler asks for.
    /// </summary>
    [TestCase("FilePropertyId", "#_fileProperty")]
    [TestCase("FilePropertyGroup", "#_filePropertyGroup")]
    [TestCase("FilePropertyNoteKind", "#_filePropertyNote")]
    public void EveryFilePropertyNameHasText(string enumName, string keyPrefix)
    {
        string source = File.ReadAllText(Path.Combine(Repo.Src, "OcadVersioner.Core", "FileProperties.cs"));
        string body = Regex.Match(source, $@"enum {enumName}\s*\{{(.*?)\}}", RegexOptions.Singleline).Groups[1].Value;
        string[] names = [.. Regex.Matches(Regex.Replace(body, "//.*", ""), @"\w+").Select(m => m.Value)];

        Assert.That(names, Is.Not.Empty);
        Assert.That(names.Select(name => keyPrefix + name),
                    Is.SubsetOf(Read(Path.Combine(BlazorFolder, "en.json")).Keys));
    }

    private static Dictionary<string, string> Read(string path)
        => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
}
