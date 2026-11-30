namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayRoutingSetsTests
{
    [Test]
    public void IsAutomatic_ShouldMeanTheSetSvoRayWrites()
    {
        var settings = new SvoRayItem { RoutingId = "svoray-id" };

        SvoRayRoutingSets.IsAutomatic(new RoutingItem { Id = "svoray-id", Remarks = "renamed" }, settings).Should().BeTrue();
        SvoRayRoutingSets.IsAutomatic(new RoutingItem { Id = "other", Remarks = "V4-Global" }, settings).Should().BeFalse();
        // ApplyAsync takes over a set under SvoRay's name while its settings point at none.
        SvoRayRoutingSets.IsAutomatic(new RoutingItem { Id = "other", Remarks = "svoray " }, new SvoRayItem()).Should().BeTrue();
        SvoRayRoutingSets.IsAutomatic(null, settings).Should().BeFalse();
    }

    [Test]
    public void IsReservedName_ShouldIgnoreCaseAndSpaces()
    {
        SvoRayRoutingSets.IsReservedName(" SVORAY ").Should().BeTrue();
        SvoRayRoutingSets.IsReservedName("SvoRay (copy)").Should().BeFalse();
        SvoRayRoutingSets.IsReservedName(null).Should().BeFalse();
    }

    [Test]
    public void CopyName_ShouldNeverTakeAnExistingName()
    {
        SvoRayRoutingSets.CopyName("SvoRay", ["SvoRay"], "copy").Should().Be("SvoRay (copy)");
        SvoRayRoutingSets.CopyName("SvoRay", ["SvoRay", "svoray (COPY)", "SvoRay (copy 2)"], "copy").Should().Be("SvoRay (copy 3)");
        SvoRayRoutingSets.CopyName(null, [], "copy").Should().Be("SvoRay (copy)");
    }

    [Test]
    public void BuildCopy_ShouldCopyRulesAndOptions_UnderNewIds_Inactive_AndLast()
    {
        var rules = new List<RulesItem>
        {
            new() { Id = "r1", OutboundTag = Global.DirectTag, Domain = ["example.com"], Remarks = "first" },
            new() { Id = "r2", OutboundTag = Global.ProxyTag, Port = "443", Enabled = false },
        };
        var source = new RoutingItem
        {
            Id = "svoray-id",
            Remarks = "SvoRay",
            RuleSet = JsonUtils.Serialize(rules, false),
            RuleNum = 2,
            DomainStrategy = Global.IPIfNonMatch,
            DomainStrategy4Singbox = "prefer_ipv4",
            CustomIcon = "icon.png",
            CustomRulesetPath4Singbox = "rules.json",
            Url = "https://example.com/rules.json",
            Sort = 3,
            IsActive = true,
            Locked = true,
        };
        var existing = new List<RoutingItem> { source, new() { Id = "b", Remarks = "Other", Sort = 7 } };

        var copy = SvoRayRoutingSets.BuildCopy(source, existing, "copy");

        copy.Id.Should().BeEmpty("the store gives it an id of its own");
        copy.Remarks.Should().Be("SvoRay (copy)");
        copy.IsActive.Should().BeFalse();
        copy.Locked.Should().BeFalse();
        copy.Sort.Should().Be(8);
        copy.RuleNum.Should().Be(2);
        copy.DomainStrategy.Should().Be(Global.IPIfNonMatch);
        copy.DomainStrategy4Singbox.Should().Be("prefer_ipv4");
        copy.CustomIcon.Should().Be("icon.png");
        copy.CustomRulesetPath4Singbox.Should().Be("rules.json");
        copy.Url.Should().Be(source.Url);

        var copied = JsonUtils.Deserialize<List<RulesItem>>(copy.RuleSet)!;
        copied.Select(rule => rule.Remarks).Should().Equal("first", null);
        copied[0].Domain.Should().Equal("example.com");
        copied[1].Enabled.Should().BeFalse();
        copied.Select(rule => rule.Id).Should().OnlyHaveUniqueItems()
            .And.NotContain(["r1", "r2"]);
        source.RuleSet.Should().Be(JsonUtils.Serialize(rules, false), "the source is left as it was");
    }

    [Test]
    public void BuildCopy_OfAnEmptySet_ShouldHaveNoRules()
    {
        var copy = SvoRayRoutingSets.BuildCopy(new RoutingItem { Remarks = "Empty" }, [], "copy");

        copy.RuleNum.Should().Be(0);
        copy.Sort.Should().Be(1);
        JsonUtils.Deserialize<List<RulesItem>>(copy.RuleSet).Should().BeEmpty();
    }
}
