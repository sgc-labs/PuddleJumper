// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The person's rights on a service: query, start, stop, read and, for a Snowflake proxy, pause and continue; nothing that configures it.</summary>
public sealed class ServiceSddlTests
{
    private const string User = "S-1-5-21-1111-2222-3333-1001";
    private const string Other = "S-1-5-21-1111-2222-3333-1002";

    // as `sc sdshow` writes a typical service: system, administrators, interactive and service users
    private const string Typical = "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)";

    [Fact]
    public void GrantingAppendsOneRuleAndKeepsTheRest()
    {
        string s = ServiceSddl.WithUser(Typical, User, grant: true, ServiceSddl.StartStopPauseRights);
        Assert.Equal(Typical + $"(A;;CCLCSWRPWPDTLORC;;;{User})", s);
    }

    [Fact]
    public void ThePeopleGrantedAreOnlyThoseGivenSetupsRights()
    {
        Assert.Empty(ServiceSddl.PeopleGranted(Typical));   // Windows' own rules never have exactly these rights
        string both = ServiceSddl.WithUser(ServiceSddl.WithUser(Typical, User, grant: true, ServiceSddl.StartStopPauseRights), Other, grant: true);
        Assert.Equal([User, Other], ServiceSddl.PeopleGranted(both));
        Assert.Empty(ServiceSddl.PeopleGranted(Typical + $"(D;;CCLCSWRPWPDTLORC;;;{User})(A;OI;CCLCSWRPWPDTLORC;;;{Other})"));   // a deny, or a rule with flags, is not setup's
        Assert.Equal(["LA"], ServiceSddl.PeopleGranted(Typical + "(A;;CCLCSWRPWPDTLORC;;;LA)S:(AU;FA;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;WD)"));
        _ = Assert.Throws<ArgumentException>(() => ServiceSddl.PeopleGranted("not a service's rules"));
    }

    /// <summary>Every standard account gets this rule. One right more, such as DC (change the configuration), would let each of them run a program as the system.</summary>
    [Fact]
    public void EveryoneSignedInGetsExactlyTheseSevenRights()
    {
        string s = ServiceSddl.WithEveryone(Typical, grant: true);
        Assert.Equal(Typical + "(A;;CCLCSWRPDTLORC;;;IU)", s);
        string[] rights = [.. ServiceSddl.EveryoneRule.Split(';')[2].Chunk(2).Select(c => new string(c))];
        Assert.Equal(["CC", "LC", "SW", "RP", "DT", "LO", "RC"], rights);   // query the configuration, the state and what depends on it, start, pause and continue, ask it to report, read its rules
        Assert.Empty(rights.Intersect(["DC", "WP", "CR", "SD", "WD", "WO", "GA", "GW", "GX", "GR"]));
    }

    [Fact]
    public void EveryonesRuleIsAddedOnceAndTakenAwayAloneAndLeavesTheRest()
    {
        string withPerson = ServiceSddl.WithUser(Typical, User, true, ServiceSddl.StartStopPauseRights);
        string once = ServiceSddl.WithEveryone(withPerson, grant: true);
        Assert.Equal(once, ServiceSddl.WithEveryone(once, grant: true));
        Assert.Equal(withPerson, ServiceSddl.WithEveryone(once, grant: false));   // Windows' own rule for the same group is still there
        Assert.Equal([User], ServiceSddl.PeopleGranted(once));                    // a group is never one of the people
    }

    [Fact]
    public void ARelaysRightsHaveNoPauseAndContinue()
    {
        string s = ServiceSddl.WithUser(Typical, User, grant: true);
        Assert.EndsWith($"(A;;CCLCSWRPWPLORC;;;{User})", s, StringComparison.Ordinal);
        Assert.DoesNotContain("DTLORC", s, StringComparison.Ordinal);
    }

    [Fact]
    public void GrantingAgainReplacesTheEarlierRuleNotAddsAnother()
    {
        string once = ServiceSddl.WithUser(Typical, User, true, ServiceSddl.StartStopRights);
        string twice = ServiceSddl.WithUser(once, User, true, ServiceSddl.StartStopPauseRights);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(twice, System.Text.RegularExpressions.Regex.Escape(User)));
        Assert.Contains("CCLCSWRPWPDTLORC", twice, StringComparison.Ordinal);
    }

    [Fact]
    public void RevokingTakesTheAccountsRulesAwayAndAddsNone()
    {
        string granted = ServiceSddl.WithUser(Typical, User, true);
        Assert.Equal(Typical, ServiceSddl.WithUser(granted, User, grant: false));
    }

    [Fact]
    public void AnotherAccountsRuleIsNeverTouched()
    {
        string withOther = ServiceSddl.WithUser(Typical, Other, true);
        string both = ServiceSddl.WithUser(withOther, User, true);
        Assert.Contains($"(A;;CCLCSWRPWPLORC;;;{Other})", both, StringComparison.Ordinal);
        Assert.DoesNotContain(User, ServiceSddl.WithUser(both, User, false), StringComparison.Ordinal);
        Assert.Contains(Other, ServiceSddl.WithUser(both, User, false), StringComparison.Ordinal);
    }

    [Fact]
    public void OwnerGroupFlagsAndTheSaclAreKept()
    {
        const string full = "O:SYG:SYD:PAI(A;;CCLCSWRPWPDTLOCRRC;;;SY)S:(AU;FA;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;WD)";
        string s = ServiceSddl.WithUser(full, User, true);
        Assert.StartsWith("O:SYG:SYD:PAI(A;;CCLCSWRPWPDTLOCRRC;;;SY)", s, StringComparison.Ordinal);
        Assert.EndsWith($"(A;;CCLCSWRPWPLORC;;;{User})S:(AU;FA;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;WD)", s, StringComparison.Ordinal);
    }

    [Fact]
    public void ThisPcsAdministratorIsAddedAndRemovedAsLa()
    {
        // Windows writes RID 500 as LA only for this PC's own accounts, so the SID is built from this PC's own account domain
        System.Security.Principal.SecurityIdentifier? domain = System.Security.Principal.WindowsIdentity.GetCurrent().User?.AccountDomainSid;
        if (domain is null) { return; }
        string admin500 = domain.Value + "-500";
        if (ServiceSddl.Trustee(admin500) != "LA") { return; }   // a domain account here: LA is not what Windows writes, and there is nothing to check
        string s = ServiceSddl.WithUser(Typical, admin500, true);
        Assert.EndsWith("(A;;CCLCSWRPWPLORC;;;LA)", s, StringComparison.Ordinal);
        Assert.Equal(Typical, ServiceSddl.WithUser(s, admin500, false));
    }
    [Fact]
    public void AnAccountThatIsWrittenAsItsSidIsWrittenAsItsSid()
    {
        Assert.Equal(User, ServiceSddl.Trustee(User));
    }

    [Theory]
    [InlineData("S-1-5-18")]                          // SYSTEM
    [InlineData("S-1-5-32-544")]                      // Administrators
    [InlineData("S-1-5-21-1-2-3")]                    // too few numbers
    [InlineData("S-1-5-21-1-2-3-4-5")]                // too many
    [InlineData("WD")]
    [InlineData("S-1-5-21-1-2-3-4)(A;;GA;;;WD")]      // an attempt to add a rule
    [InlineData("S-1-5-21-1-2-3-4\n")]                // a trailing newline
    [InlineData("")]
    public void ASidThatIsNotAUserAccountIsRefused(string sid)
    {
        Assert.Throws<ArgumentException>(() => ServiceSddl.WithUser(Typical, sid, true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not sddl")]
    [InlineData("O:SY")]                              // no DACL
    [InlineData("D:(A;;GA;;;WD")]                     // unbalanced
    public void PermissionsThatAreNotAServiceDaclAreRefused(string sddl)
    {
        Assert.Throws<ArgumentException>(() => ServiceSddl.WithUser(sddl, User, true));
    }

    [Fact]
    public void RightsOtherThanTheTwoGrantsAreRefused()
    {
        ArgumentException refused = Assert.Throws<ArgumentException>(() => ServiceSddl.WithUser(Typical, User, true, "GA"));
        Assert.StartsWith("Rights Puddle Jumper does not grant.", refused.Message, StringComparison.Ordinal);   // names this app, not another
        Assert.Throws<ArgumentException>(() => ServiceSddl.WithUser(Typical, User, true, "CCDCLCSWRPWPDTLOCRSDRCWDWO"));   // full control
    }
}