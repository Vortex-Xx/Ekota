using Ekota.Core.Contracts;
using Ekota.Core.Intake;

namespace Ekota.Api.Tests;

public class SmsParserTests
{
    [Theory]
    [InlineData("ekota 4821 2 1", "4821", IssueCode.Harassment, ScopeCode.Line)]
    [InlineData("EKOTA 5307 1 3", "5307", IssueCode.PayOvertime, ScopeCode.Factory)]
    [InlineData("  ekota   6150  4   2 ", "6150", IssueCode.LeaveOther, ScopeCode.Floor)]
    [InlineData("ekota\t4821\n3 1", "4821", IssueCode.Safety, ScopeCode.Line)]
    [InlineData("4821 1 1", "4821", IssueCode.PayOvertime, ScopeCode.Line)] // simulator may omit the keyword
    public void ValidReportsParse(string text, string factory, IssueCode issue, ScopeCode scope) =>
        Assert.Equal(new SmsReport(factory, issue, scope), SmsParser.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("ekota")]
    [InlineData("ekota 4821")]
    [InlineData("ekota 4821 1")]
    [InlineData("ekota 4821 5 1")]   // issue out of range
    [InlineData("ekota 4821 0 1")]
    [InlineData("ekota 4821 1 4")]   // scope out of range
    [InlineData("ekota 482 1 1")]    // factory not 4 digits
    [InlineData("ekota 48210 1 1")]
    [InlineData("ekota abcd 1 1")]
    [InlineData("ekota 4821 1 1 extra")]
    [InlineData("ekota 4821 11 1")]
    [InlineData("ekota ４８２１ 1 1")] // non-ASCII digits
    [InlineData("hello")]
    public void InvalidTextGetsHelp(string? text) => Assert.IsType<SmsInvalid>(SmsParser.Parse(text));

    [Theory]
    [InlineData("ekota status 7Q2K", "7Q2K")]
    [InlineData("Ekota STATUS 7q2k", "7Q2K")]
    [InlineData("status 7Q2K", "7Q2K")]
    public void StatusParses(string text, string refCode) => Assert.Equal(new SmsStatus(refCode), SmsParser.Parse(text));

    [Theory]
    [InlineData("ekota status")]
    [InlineData("ekota status 7Q2")]
    [InlineData("ekota status 0O1I")] // characters outside the ref alphabet
    public void BadStatusGetsHelp(string text) => Assert.IsType<SmsInvalid>(SmsParser.Parse(text));

    [Fact]
    public void RefCodesAreWellFormed()
    {
        for (var i = 0; i < 500; i++) Assert.True(RefCodes.IsWellFormed(RefCodes.New()));
    }
}
