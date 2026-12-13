using MacUI.Sharp.Localization;
using Xunit;

namespace MacUI.Sharp.Tests.Localization;

public sealed class MacLocalizationTests
{
    [Fact]
    public void MacLocalization_SwitchesBetweenChineseAndEnglishAndNotifies()
    {
        var loc = new MacLocalization();
        var observed = new List<string>();
        loc.LanguageChanged += lang => observed.Add(lang);

        Assert.Equal(MacLocalization.ChineseSimplified, loc.CurrentLanguage);
        Assert.True(loc.IsChinese);
        Assert.Equal("取消", loc.Get("common.cancel"));
        Assert.Equal("液态玻璃", loc.Get("theme.liquidGlass"));

        string toggled = loc.ToggleChineseEnglish();
        Assert.Equal(MacLocalization.English, toggled);
        Assert.False(loc.IsChinese);
        Assert.Equal("Cancel", loc.Get("common.cancel"));
        Assert.Equal("Liquid Glass", loc.Get("theme.liquidGlass"));
        Assert.Single(observed);
        Assert.Equal("en-US", observed[0]);

        // Setting equivalent alias should not fire duplicate change events
        loc.CurrentLanguage = "en";
        Assert.Single(observed);

        loc.CurrentLanguage = "zh";
        Assert.True(loc.IsChinese);
        Assert.Equal(2, observed.Count);
        Assert.Equal("zh-CN", observed[1]);
    }

    [Fact]
    public void MacLocalization_CustomDictionariesFallbackAndFormattingWork()
    {
        var loc = new MacLocalization();
        loc.RegisterDictionary("en-US", new Dictionary<string, string>
        {
            ["demo.greeting"] = "Hello {0} ({1} controls)",
            ["demo.onlyEn"] = "English Fallback"
        });
        loc.RegisterDictionary("zh-CN", new Dictionary<string, string>
        {
            ["demo.greeting"] = "你好 {0}（共 {1} 个控件）"
        });
        loc.SetTranslation("ja-JP", "demo.greeting", "こんにちは {0} ({1})");

        loc.CurrentLanguage = "zh-CN";
        Assert.Equal("你好 MacUI（共 117 个控件）", loc.Format("demo.greeting", "MacUI", 117));
        Assert.Equal("English Fallback", loc.Get("demo.onlyEn"));
        Assert.Equal("自定义回退", loc.Get("demo.missing", "自定义回退"));
        Assert.Equal("中文", loc.Pick("中文", "English"));

        loc.CurrentLanguage = "ja-JP";
        Assert.Contains("ja-JP", loc.SupportedLanguages);
        Assert.Equal("こんにちは MacUI (117)", loc.Format("demo.greeting", "MacUI", 117));
        Assert.Equal("English", loc.Pick("中文", "English"));
    }
}
