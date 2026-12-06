namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayRussiaOfferTests
{
    [Test]
    public void ShouldOffer_ShouldAskOnceForAnEmptyList()
    {
        var settings = new SvoRayItem();

        SvoRayRussiaOffer.ShouldOffer(settings, serverRoutingApplies: false).Should().BeTrue();

        settings.RussiaSetOffered = true;
        SvoRayRussiaOffer.ShouldOffer(settings, serverRoutingApplies: false).Should().BeFalse();
    }

    [Test]
    public void ShouldOffer_ShouldLeaveUsersWithRulesAlone()
    {
        var settings = new SvoRayItem { RuleDomains = ["example.com"] };

        SvoRayRussiaOffer.ShouldOffer(settings, serverRoutingApplies: false).Should().BeFalse();
    }

    [Test]
    public void ShouldOffer_ShouldNotAskWhenTheSubscriptionBringsItsRules()
    {
        var settings = new SvoRayItem();

        SvoRayRussiaOffer.ShouldOffer(settings, serverRoutingApplies: true).Should().BeFalse();

        settings.UseServerRouting = false;
        SvoRayRussiaOffer.ShouldOffer(settings, serverRoutingApplies: true).Should().BeTrue();
    }

    [Test]
    public void ShouldOffer_ShouldNotAskInTheProxyListedMode()
    {
        // Adding to that list would flip what it means.
        var settings = new SvoRayItem { RoutingMode = ESvoRayRoutingMode.ProxyListed };

        SvoRayRussiaOffer.ShouldOffer(settings, serverRoutingApplies: false).Should().BeFalse();
        SvoRayRussiaOffer.ShouldOffer(null, serverRoutingApplies: false).Should().BeFalse();
    }

    [Test]
    public void ShouldOffer_ShouldNotAskWhenTheListIsSwitchedOff()
    {
        // The user chose not to use the list: an offer to fill it would nag.
        var settings = new SvoRayItem { RoutingMode = ESvoRayRoutingMode.ListOff };

        SvoRayRussiaOffer.ShouldOffer(settings, serverRoutingApplies: false).Should().BeFalse();
    }

    [Test]
    public void Accept_ShouldFillAnEmptyListWithThePresetAndTheMaintainedList()
    {
        var settings = new SvoRayItem();

        var added = SvoRayRussiaOffer.Accept(settings, ["extra.example.com"]);

        added.Should().Be(SvoRayRoutingHandler.RussiaPreset.Count + 1);
        settings.RuleDomains.Should().Contain("gosuslugi.ru").And.Contain("extra.example.com");
        settings.RoutingMode.Should().Be(ESvoRayRoutingMode.BypassListed);
        settings.RussiaSetOffered.Should().BeTrue();
    }

    [Test]
    public void Accept_ShouldNeverTouchAListThatIsNotEmpty()
    {
        var settings = new SvoRayItem { RuleDomains = ["mine.example.com"] };

        SvoRayRussiaOffer.Accept(settings, null).Should().Be(0);

        settings.RuleDomains.Should().Equal("mine.example.com");
    }
}
