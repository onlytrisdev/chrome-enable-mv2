using System.Globalization;
using System.Text.RegularExpressions;
using Mv2Enabler_Gui;

namespace Mv2Enabler.Tests;

public sealed class LocalizationTests
{
    [Theory]
    [InlineData("ru", "ru")]
    [InlineData("ru-RU", "ru")]
    [InlineData("RU-kz", "ru")]
    [InlineData("rubbish", "en")]
    [InlineData("vi-VN", "vi")]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("en-GB", "en")]
    [InlineData("fr", "en")]
    public void WindowsCultureAndSavedChoiceSelectTheExpectedLanguage(string culture, string expected) =>
        Assert.Equal(expected, LocalizationService.NormalizeLanguage(culture));

    [Theory]
    [InlineData("vi")]
    [InlineData("zh-CN")]
    [InlineData("ru")]
    public void CatalogNeedsEveryKeyAndFormattingArgumentWithoutEnglishFallback(string language)
    {
        var english = LocalizationService.Translations["en"];
        var localized = LocalizationService.Translations[language];
        Assert.Equal(english.Keys.Order(), localized.Keys.Order());
        foreach (var (key, template) in english)
        {
            var translation = localized[key];
            Assert.False(string.IsNullOrWhiteSpace(translation), key);
            Assert.Equal(Placeholders(template), Placeholders(translation));
            var formatted = string.Format(CultureInfo.GetCultureInfo(language), translation, 123, 456);
            if (language == "ru") Assert.Matches("[А-Яа-яЁё]", formatted);
        }

        static string[] Placeholders(string text) =>
            Regex.Matches(text, @"\{\d+\}").Select(match => match.Value).Order().ToArray();
    }
}
