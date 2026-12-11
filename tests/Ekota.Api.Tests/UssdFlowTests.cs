using System.Text;
using Ekota.Core;
using Ekota.Core.Contracts;
using Ekota.Core.Intake;

namespace Ekota.Api.Tests;

public class UssdFlowTests
{
    [Theory]
    [InlineData("*213*123*4821#", "4821")]
    [InlineData("*213*123*5307#", "5307")]
    [InlineData(" *213*123*6150# ", "6150")]
    [InlineData("*213*123#", null)]
    [InlineData("*213*123*48#", null)]
    [InlineData("*213#", null)]
    [InlineData("", null)]
    public void FactoryComesFromTheDialString(string dialled, string? factory) =>
        Assert.Equal(factory, UssdFlow.FactoryFromDialString(dialled));

    [Fact]
    public void DialWithFactoryShowsScreen1()
    {
        var step = Assert.IsType<UssdContinue>(UssdFlow.Start("*213*123*4821#"));
        Assert.Equal(Messages.UssdScreen1("4821"), step.Screen);
        Assert.Equal(UssdStage.AskIssue, step.Session.Stage);
    }

    [Fact]
    public void FullReportPathSubmits()
    {
        var s = Assert.IsType<UssdContinue>(UssdFlow.Start("*213*123#"));
        Assert.Equal(Messages.UssdAskFactory, s.Screen);
        s = Assert.IsType<UssdContinue>(UssdFlow.Next(s.Session, "4821"));
        Assert.Equal(Messages.UssdScreen1("4821"), s.Screen);
        s = Assert.IsType<UssdContinue>(UssdFlow.Next(s.Session, "2")); // input 2 -> issue 1 (Pay/OT)
        Assert.Equal(Messages.UssdScreen2, s.Screen);
        var submit = Assert.IsType<UssdSubmit>(UssdFlow.Next(s.Session, "1"));
        Assert.Equal(new UssdSubmit("4821", IssueCode.PayOvertime, ScopeCode.Line), submit);
    }

    [Theory]
    [InlineData("2", IssueCode.PayOvertime)]
    [InlineData("3", IssueCode.Harassment)]
    [InlineData("4", IssueCode.Safety)]
    [InlineData("5", IssueCode.LeaveOther)]
    public void IssueIsInputMinusOne(string input, IssueCode issue)
    {
        var s = Assert.IsType<UssdContinue>(UssdFlow.Start("*213*123*4821#"));
        s = Assert.IsType<UssdContinue>(UssdFlow.Next(s.Session, input));
        Assert.Equal(issue, s.Session.Issue);
    }

    [Fact]
    public void NoProblemEndsWithThanks()
    {
        var s = Assert.IsType<UssdContinue>(UssdFlow.Start("*213*123*4821#"));
        Assert.Equal(Messages.UssdThanks, Assert.IsType<UssdEnd>(UssdFlow.Next(s.Session, "1")).Screen);
    }

    [Theory]
    [InlineData(UssdStage.AskFactory, "12")]
    [InlineData(UssdStage.AskIssue, "6")]
    [InlineData(UssdStage.AskIssue, "")]
    [InlineData(UssdStage.AskScope, "4")]
    [InlineData(UssdStage.AskScope, "x")]
    public void InvalidInputReshowsTheScreenWithPrefix(UssdStage stage, string input)
    {
        var session = new UssdSession(stage, stage == UssdStage.AskFactory ? null : "4821",
            stage == UssdStage.AskScope ? IssueCode.Safety : null);
        var step = Assert.IsType<UssdContinue>(UssdFlow.Next(session, input));
        Assert.StartsWith(Messages.InvalidPrefix, step.Screen);
        Assert.Equal(session, step.Session);
    }

    [Fact]
    public void ExpiredSessionStartsOver() =>
        Assert.Equal(Messages.UssdAskFactory, Assert.IsType<UssdContinue>(UssdFlow.Next(null, "2")).Screen);

    /// <summary>
    /// Walks every input sequence up to depth 6. Every screen is ASCII and under 160 characters, and from
    /// every state reached the shortest valid continuation ends the session (mt-fin) within 3 more keys.
    /// </summary>
    [Fact]
    public void EveryPathEndsAndEveryScreenIsAsciiUnder160()
    {
        string[] keys = ["1", "2", "3", "4", "5", "6", "0", "x", "", "4821"];
        var frontier = new List<UssdStep> { UssdFlow.Start("*213*123*4821#"), UssdFlow.Start("*213*123#") };
        for (var depth = 0; depth < 6; depth++)
        {
            var next = new List<UssdStep>();
            foreach (var step in frontier)
            {
                AssertScreenOk(step);
                if (step is not UssdContinue c) continue;
                Assert.True(EndsWithin(c.Session, 3), $"No way to finish from {c.Session}");
                next.AddRange(keys.Select(k => UssdFlow.Next(c.Session, k)));
            }
            frontier = next.Distinct().ToList();
        }
    }

    private static bool EndsWithin(UssdSession session, int steps)
    {
        if (steps == 0) return false;
        foreach (var key in new[] { "4821", "1", "2" })
        {
            var step = UssdFlow.Next(session, key);
            if (step is UssdEnd or UssdSubmit) return true;
            if (step is UssdContinue c && c.Session != session && EndsWithin(c.Session, steps - 1)) return true;
        }
        return false;
    }

    private static void AssertScreenOk(UssdStep step)
    {
        var screen = step switch
        {
            UssdContinue c => c.Screen,
            UssdEnd e => e.Screen,
            UssdSubmit => Messages.UssdSealed("7Q2K"),
            _ => throw new InvalidOperationException(),
        };
        Assert.True(screen.Length < 160, $"Too long ({screen.Length}): {screen}");
        Assert.True(Encoding.UTF8.GetByteCount(screen) == screen.Length, $"Non-ASCII: {screen}");
    }
}
