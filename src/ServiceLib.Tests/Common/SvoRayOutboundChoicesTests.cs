namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayOutboundChoicesTests
{
    private static ProfileItemModel Profile(string remarks, EConfigType type = EConfigType.VLESS, string address = "host.example", string sub = "") => new()
    {
        Remarks = remarks,
        ConfigType = type,
        Address = address,
        Port = 443,
        SubRemarks = sub,
    };

    [Test]
    public void WithoutAQuery_ShouldListTheBuiltInTagsFirst_ThenTheProfiles()
    {
        var choices = SvoRayOutboundChoices.Filter([Profile("Amsterdam"), Profile("Berlin")], null);

        choices.Select(choice => choice.Tag).Should().Equal(Global.ProxyTag, Global.DirectTag, Global.BlockTag, "Amsterdam", "Berlin");
        choices.Take(3).Should().OnlyContain(choice => choice.IsBuiltIn && choice.Detail == null);
        choices[3].Detail.Should().Be("VLESS · host.example:443");
    }

    [Test]
    public void ShouldLeaveOutCustomConfigsAndNamelessProfiles()
    {
        var choices = SvoRayOutboundChoices.Filter([Profile("Custom", EConfigType.Custom), Profile(""), Profile("Kept")], null);

        choices.Where(choice => !choice.IsBuiltIn).Select(choice => choice.Tag).Should().Equal("Kept");
    }

    [Test]
    public void Query_ShouldMatchNameAddressOrSubscription_WithoutCase()
    {
        var profiles = new[]
        {
            Profile("Amsterdam", address: "nl.example"),
            Profile("Berlin", address: "de.example", sub: "Provider"),
            Profile("Paris", address: "fr.example"),
        };

        SvoRayOutboundChoices.Filter(profiles, "AMSTER").Select(choice => choice.Tag).Should().Equal("Amsterdam");
        SvoRayOutboundChoices.Filter(profiles, "de.example").Select(choice => choice.Tag).Should().Equal("Berlin");
        SvoRayOutboundChoices.Filter(profiles, "provider").Select(choice => choice.Tag).Should().Equal("Berlin");
        SvoRayOutboundChoices.Filter(profiles, "dir").Select(choice => choice.Tag).Should().Equal(Global.DirectTag);
    }

    [Test]
    public void SharedNames_ShouldBeListedOnce_AndMarked()
    {
        var choices = SvoRayOutboundChoices.Filter([Profile("Same"), Profile("Same", address: "other.example"), Profile("Unique")], null)
            .Where(choice => !choice.IsBuiltIn)
            .ToList();

        choices.Select(choice => choice.Tag).Should().Equal("Same", "Unique");
        choices[0].IsAmbiguous.Should().BeTrue();
        choices[1].IsAmbiguous.Should().BeFalse();
    }

    [Test]
    public void Names_ShouldBeKeptExactly_SinceTheCoreMatchesThemExactly()
    {
        var choices = SvoRayOutboundChoices.Filter([Profile("Berlin "), Profile("Berlin")], null)
            .Where(choice => !choice.IsBuiltIn)
            .ToList();

        choices.Select(choice => choice.Tag).Should().Equal("Berlin ", "Berlin");
        choices.Should().OnlyContain(choice => !choice.IsAmbiguous);
    }

    [Test]
    public void ShouldStopAtTheLimit()
    {
        var profiles = Enumerable.Range(0, SvoRayOutboundChoices.MaxProfiles + 50).Select(i => Profile($"Server {i}"));

        SvoRayOutboundChoices.Filter(profiles, null).Count(choice => !choice.IsBuiltIn).Should().Be(SvoRayOutboundChoices.MaxProfiles);
    }
}
