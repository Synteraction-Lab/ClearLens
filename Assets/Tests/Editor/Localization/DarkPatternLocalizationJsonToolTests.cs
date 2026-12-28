using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DarkPattern.Localization.Editor;
using NUnit.Framework;

public class DarkPatternLocalizationJsonToolTests : EnglishLocaleTestBase
{
    private string _tempDirectory;

    [SetUp]
    public void SetUp()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"darkpattern-localization-json-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    [TearDown]
    public void TearDown()
    {
        if (!string.IsNullOrWhiteSpace(_tempDirectory) && Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    [Test]
    public void ValidateJsonFile_FlagsDuplicateKeysAndUndeclaredPlaceholders()
    {
        string path = Path.Combine(_tempDirectory, "darkpattern_test.json");
        File.WriteAllText(path, @"{
  ""table"": ""darkpattern_test"",
  ""sourceLocale"": ""en"",
  ""locales"": [""en"", ""zh-Hans""],
  ""entries"": [
    {
      ""key"": ""sample.key"",
      ""context"": ""Test entry."",
      ""maxLength"": 0,
      ""placeholders"": [""{0}""],
      ""values"": {
        ""en"": ""Hello {0}"",
        ""zh-Hans"": ""你好 {1}""
      }
    },
    {
      ""key"": ""sample.key"",
      ""context"": ""Duplicate entry."",
      ""maxLength"": 0,
      ""placeholders"": [],
      ""values"": {
        ""en"": ""Duplicate"",
        ""zh-Hans"": ""重复""
      }
    }
  ]
}");

        var messages = DarkPatternLocalizationJsonTool.ValidateJsonFile(path);

        Assert.That(messages.Any(message => message.Contains("duplicate key 'sample.key'")), Is.True);
        Assert.That(messages.Any(message => message.Contains("uses undeclared placeholder(s) {1}")), Is.True);
    }

    [Test]
    public void ValidateJsonFile_AllowsLocalesToUseSubsetOfDeclaredPlaceholders()
    {
        string path = Path.Combine(_tempDirectory, "darkpattern_test.json");
        File.WriteAllText(path, @"{
  ""table"": ""darkpattern_test"",
  ""sourceLocale"": ""en"",
  ""locales"": [""en"", ""zh-Hans"", ""qps-ploc""],
  ""entries"": [
    {
      ""key"": ""sample.summary"",
      ""context"": ""Summary. {0}=count, {1}=total, {2:P0}=discount."",
      ""maxLength"": 0,
      ""placeholders"": [""{0}"", ""{1}"", ""{2:P0}""],
      ""values"": {
        ""en"": ""Static localized summary."",
        ""zh-Hans"": ""已检查{0}件商品。"",
        ""qps-ploc"": ""[!! {0} of {1} items at {2:P0}. !!]""
      }
    }
  ]
}");

        var messages = DarkPatternLocalizationJsonTool.ValidateJsonFile(path);

        Assert.That(messages.Where(message => message.Contains("ERROR:")), Is.Empty);
    }

    [Test]
    public void ValidateJsonFile_FlagsMissingLocaleAndMaxLength()
    {
        string path = Path.Combine(_tempDirectory, "darkpattern_test.json");
        File.WriteAllText(path, @"{
  ""table"": ""darkpattern_test"",
  ""sourceLocale"": ""en"",
  ""locales"": [""en"", ""zh-Hans""],
  ""entries"": [
    {
      ""key"": ""sample.short"",
      ""context"": ""Test entry."",
      ""maxLength"": 4,
      ""placeholders"": [],
      ""values"": {
        ""en"": ""Too long""
      }
    }
  ]
}");

        var messages = DarkPatternLocalizationJsonTool.ValidateJsonFile(path);

        Assert.That(messages.Any(message => message.Contains("missing locale 'zh-Hans'")), Is.True);
        Assert.That(messages.Any(message => message.Contains("longer than maxLength 4")), Is.True);
    }

    [Test]
    public void ValidateJsonFile_FlagsGeneratedStableSuffixesInItemBaseNames()
    {
        string path = Path.Combine(_tempDirectory, "darkpattern_items.json");
        File.WriteAllText(path, @"{
  ""table"": ""darkpattern_items"",
  ""sourceLocale"": ""en"",
  ""locales"": [""en"", ""zh-Hans""],
  ""entries"": [
    {
      ""key"": ""item.chips_001.name"",
      ""context"": ""Product name shown on price tags."",
      ""maxLength"": 18,
      ""placeholders"": [],
      ""values"": {
        ""en"": ""Chips #1"",
        ""zh-Hans"": ""薯片 #1""
      }
    }
  ]
}");

        var messages = DarkPatternLocalizationJsonTool.ValidateJsonFile(path);

        Assert.That(messages.Any(message => message.Contains("contains generated stable suffix")), Is.True);
    }

    [Test]
    public void SceneYamlLineReader_DoesNotReadNextLineForEmptyProductId()
    {
        string block = @"  priceTagNameOverride: 
  stablePriceTagId: 269
  productId: 
  originalPrice: 0
  discount: 0";

        MethodInfo method = typeof(DarkPatternLocalizationJsonTool).GetMethod(
            "ReadSerializedLineValue",
            BindingFlags.NonPublic | BindingFlags.Static);

        Assert.That(method, Is.Not.Null);
        string productId = (string)method.Invoke(null, new object[] { block, "productId" });
        string originalPrice = (string)method.Invoke(null, new object[] { block, "originalPrice" });

        Assert.That(productId, Is.EqualTo(string.Empty));
        Assert.That(originalPrice, Is.EqualTo("0"));
    }

    [Test]
    public void ValidateSceneLocalizationSync_MainSceneProductIdsHaveJsonEntries()
    {
        var messages = DarkPatternLocalizationJsonTool.ValidateSceneLocalizationSync();

        Assert.That(messages.Where(message => message.Contains("ERROR:")), Is.Empty);
    }
}
