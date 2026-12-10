namespace Mv2Enabler.Tests;

public sealed class UiTestDiagnosticsTests
{
    [Fact]
    public void SelectsPreferredExtensionTargetAcrossBackgroundAndPageTypes()
    {
        const string id = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var targets = new[]
        {
            new DevToolsTarget("1", "page", "Options", $"chrome-extension://{id}/options.html", "ws://127.0.0.1:9222/devtools/page/1"),
            new DevToolsTarget("2", "background_page", "MV2 Gate Smoke Test", $"chrome-extension://{id}/_generated_background_page.html", "ws://127.0.0.1:9222/devtools/page/2")
        };

        var selected = UiFunctionalTestService.SelectExtensionTarget(targets, id);
        Assert.NotNull(selected);
        Assert.Equal("background_page", selected.Type);
        Assert.Equal("2", selected.Id);
    }

    [Fact]
    public void RefusesRuntimeEvaluateOnPrivilegedWebUiSchemes()
    {
        var chromeUi = new DevToolsTarget("1", "page", "Extensions", "chrome://extensions/", "ws://127.0.0.1:9222/devtools/page/1");
        var yandexUi = new DevToolsTarget("2", "page", "Extensions", "browser://extensions/", "ws://127.0.0.1:9222/devtools/page/2");

        Assert.Throws<InvalidOperationException>(() =>
            ChromeDevTools.EvaluateOnExtensionTarget(chromeUi, "1 + 1"));
        Assert.Throws<InvalidOperationException>(() =>
            ChromeDevTools.EvaluateOnExtensionTarget(yandexUi, "1 + 1"));
    }

    [Fact]
    public void ReadsProfileExtensionDiagnosticsWithoutModifyingProfile()
    {
        const string id = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var root = Path.Combine(Path.GetTempPath(), "mv2-profile-diag-" + Guid.NewGuid().ToString("N"));
        var defaultDir = Path.Combine(root, "Default");
        Directory.CreateDirectory(defaultDir);
        try
        {
            var prefsPath = Path.Combine(defaultDir, "Preferences");
            File.WriteAllText(prefsPath, $$"""
                {
                  "extensions": {
                    "settings": {
                      "{{id}}": {
                        "state": 1,
                        "disable_reasons": [2]
                      }
                    }
                  }
                }
                """);

            var clean = UiFunctionalTestService.ReadProfileExtensionDiagnostics(root, id);
            Assert.True(clean.FoundInPreferences);
            Assert.Equal("Preferences", clean.SourceFile);
            Assert.Equal(1, clean.State);
            Assert.Equal([2], clean.DisableReasons);
            Assert.False(clean.HasUnsupportedManifestReason);

            File.WriteAllText(prefsPath, $$"""
                {
                  "extensions": {
                    "settings": {
                      "{{id}}": {
                        "state": 0,
                        "disable_reasons": [8388608]
                      }
                    }
                  }
                }
                """);

            var disabled = UiFunctionalTestService.ReadProfileExtensionDiagnostics(root, id);
            Assert.True(disabled.FoundInPreferences);
            Assert.Equal(0, disabled.State);
            Assert.True(disabled.HasUnsupportedManifestReason);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}