using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.Authoring.Kle;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LayoutGuideTest
{
    #region Constants

    private static readonly HashSet<string> LED_IDS = new(Enum.GetNames<LedId>(), StringComparer.Ordinal);

    #endregion

    #region Helper

    private static string GetText(string topic) => LayoutGuide.Files.Single(x => x.Topic == topic).Text;

    private static IEnumerable<(string Path, string Code)> GetCodeBlocks(string language)
        => LayoutGuide.Files.SelectMany(file => Regex.Matches(file.Text, $"```{language}\n(.*?)```", RegexOptions.Singleline).Select(x => (file.Path, x.Groups[1].Value)));

    private static IEnumerable<string> GetPropertyNames(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (property.Name == "properties")
                        foreach (JsonProperty name in property.Value.EnumerateObject())
                            yield return name.Name;

                    foreach (string name in GetPropertyNames(property.Value))
                        yield return name;
                }

                break;

            case JsonValueKind.Array:
                foreach (string name in element.EnumerateArray().SelectMany(GetPropertyNames))
                    yield return name;

                break;
        }
    }

    #endregion

    #region Tests

    [TestMethod]
    public void SkillTest()
    {
        string skill = GetText("skill");
        Match frontmatter = Regex.Match(skill, "^---\nname: (.+)\ndescription: (.+)\ncompatibility: (.+)\n---\n");
        Assert.IsTrue(frontmatter.Success, "SKILL.md starts with the name, description and compatibility.");

        // The rules of agentskills.io
        string name = frontmatter.Groups[1].Value;
        Assert.AreEqual(LayoutGuide.SKILL_NAME, name);
        Assert.MatchesRegex("^[a-z0-9]+(-[a-z0-9]+)*$", name);
        Assert.IsLessThanOrEqualTo(64, name.Length);

        string description = frontmatter.Groups[2].Value;
        Assert.IsLessThanOrEqualTo(1024, description.Length);
        Assert.IsFalse(description.Contains('<') || description.Contains('>'), "The description has no tags.");
        Assert.IsLessThanOrEqualTo(500, frontmatter.Groups[3].Value.Length);

        Assert.IsLessThan(500, skill.Split('\n').Length, "SKILL.md stays short, details are in the references.");
    }

    [TestMethod]
    public void TopicsTest()
    {
        CollectionAssert.AreEqual(new[] { "skill", "format", "keyboards", "devices" }, LayoutGuide.Topics.ToArray());
        CollectionAssert.AreEqual(new[] { "SKILL.md", "references/format.md", "references/keyboards.md", "references/devices.md" }, LayoutGuide.Files.Select(x => x.Path).ToArray());

        Assert.IsTrue(LayoutGuide.TryGetTopic("Skill", out string skill));
        Assert.StartsWith("# RGB.NET device layouts\n", skill, "The topic has no metadata.");
        Assert.IsTrue(LayoutGuide.TryGetTopic("format", out string format));
        Assert.AreEqual(GetText("format"), format);
        Assert.IsFalse(LayoutGuide.TryGetTopic("mice", out _));

        foreach (LayoutGuideFile file in LayoutGuide.Files)
            Assert.DoesNotContain("\r", file.Text, file.Path);
    }

    [TestMethod]
    public void LinksTest()
    {
        HashSet<string> paths = [.. LayoutGuide.Files.Select(x => x.Path)];
        string[] links = [.. Regex.Matches(GetText("skill"), @"\]\(([^)]+)\)").Select(x => x.Groups[1].Value).Distinct()];

        Assert.HasCount(3, links);
        foreach (string link in links)
            Assert.Contains(link, paths);
    }

    [TestMethod]
    public void FormatCoversSchemaTest()
    {
        using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "DeviceLayout.v2.schema.json")));
        JsonElement definitions = schema.RootElement.GetProperty("$defs");
        string format = GetText("format");

        string[] names = [.. GetPropertyNames(schema.RootElement).Distinct()];
        Assert.IsGreaterThan(30, names.Length);
        foreach (string name in names)
            Assert.Contains($"`{name}`", format, $"The property '{name}' is not described.");

        IEnumerable<JsonElement> enums = [definitions.GetProperty("gridHeader").GetProperty("properties").GetProperty("order").GetProperty("enum"),
                                          definitions.GetProperty("ringHeader").GetProperty("properties").GetProperty("direction").GetProperty("enum"),
                                          definitions.GetProperty("deviceType").GetProperty("enum"),
                                          schema.RootElement.GetProperty("properties").GetProperty("variants").GetProperty("propertyNames").GetProperty("enum")];
        foreach (string value in enums.SelectMany(x => x.EnumerateArray()).Select(x => x.GetString()!).Append("Rectangle").Append("Circle"))
            Assert.Contains($"`{value}`", format, $"The value '{value}' is not described.");
    }

    [TestMethod]
    public void ExamplesTest()
    {
        // Whole layouts are loaded as they are, other examples are LED entries
        int count = 0;
        foreach ((string path, string code) in GetCodeBlocks("jsonc"))
        {
            string layout = code.Contains("\"format\"", StringComparison.Ordinal) ? code : $"{{ \"format\": 2, \"leds\": [ {code} ] }}";
            LayoutCheckResult result = LayoutChecker.Check(Encoding.UTF8.GetBytes(layout), path);

            Assert.IsNotNull(result.Layout, $"{path}: {string.Join(", ", result.Problems)}\n{code}");
            Assert.IsFalse(result.Problems.Any(x => x.Kind is LayoutProblemKind.UnknownLed or LayoutProblemKind.InvalidShape or LayoutProblemKind.DuplicateLed),
                           $"{path}: {string.Join(", ", result.Problems)}\n{code}");
            count++;
        }

        Assert.IsGreaterThan(10, count);
    }

    [TestMethod]
    public void IdsTest()
    {
        Regex ids = new(@"\b(Keyboard_\w+|(Mouse|Headset|Mousepad|LedStripe|LedMatrix|Mainboard|GraphicsCard|DRAM|HeadsetStand|Keypad|Fan|Speaker|Cooler|Custom)\d+)\b");
        foreach (LayoutGuideFile file in LayoutGuide.Files)
            foreach (string id in ids.Matches(file.Text).Select(x => x.Value).Distinct())
                Assert.Contains(id, LED_IDS, $"{file.Path}: '{id}' is not a LED id.");
    }

    [TestMethod]
    public void CommandsTest()
    {
        // Commands are written as code
        HashSet<string> commands = [.. LayoutCommands.Create().Subcommands.Select(x => x.Name)];
        foreach (LayoutGuideFile file in LayoutGuide.Files)
            foreach (string command in Regex.Matches(file.Text, @"`rgbnet-layout (\w+)").Select(x => x.Groups[1].Value).Distinct())
                Assert.Contains(command, commands, $"{file.Path}: 'rgbnet-layout {command}' is not a command.");
    }

    [TestMethod]
    public void LegendsTest()
    {
        foreach ((ImmutableArray<string> ids, ImmutableArray<string> legends) in KleLegends.Documented)
        {
            Assert.IsNotEmpty(legends);
            foreach (string id in ids)
                Assert.Contains(id, LED_IDS, $"'{id}' of the legends is not a LED id.");

            // The table is what the importer uses
            foreach (string legend in legends)
                CollectionAssert.AreEqual(ids.ToArray(), KleLegends.GetIds(legend, new Dictionary<string, string>()).ToArray(), legend);
        }

        string keyboards = GetText("keyboards");
        Assert.DoesNotContain("<!-- kle-legends -->", keyboards);
        Assert.Contains("\nKeyboard_Escape: \"esc\", \"escape\"\n", keyboards);
        Assert.Contains("\nKeyboard_LeftShift, Keyboard_RightShift: \"shift\", \"⇧\"\n", keyboards);
        Assert.Contains("\"| \\\\\", \"\\\\\"", keyboards, "Legends are written as JSON strings.");
    }

    #endregion
}
