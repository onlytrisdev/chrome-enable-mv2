namespace Mv2Enabler.Tests;

public sealed class BlockingCheckTests
{
    [Theory]
    [InlineData(true, true, true, false, true)]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, true, true, true, false)]
    public void BlockingNeedsPositiveControlCancellationReceiptAndServerEvidence(
        bool control, bool canceled, bool observed, bool leaked, bool expected)
    {
        Assert.Equal(expected, new BlockingCheck(control, canceled, observed, leaked).Passed);
    }

    [Fact]
    public void WrongExtensionOptionsPageOrServiceWorkerCannotProveBackgroundPersistence()
    {
        const string id = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var wrong = new DevToolsTarget("1", "background_page", "", "chrome-extension://other/page.html", null);
        var page = new DevToolsTarget("2", "page", "", $"chrome-extension://{id}/options.html", null);
        var worker = page with { Type = "service_worker" };
        var background = page with { Type = "background_page" };
        Assert.Null(UiFunctionalTestService.SelectBackground([wrong, page, worker], id));
        Assert.Same(background, UiFunctionalTestService.SelectBackground([wrong, page, worker, background], id));
    }
}
