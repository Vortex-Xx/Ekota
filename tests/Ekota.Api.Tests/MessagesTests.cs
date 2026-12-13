using System.Text;
using Ekota.Core;

namespace Ekota.Api.Tests;

public class MessagesTests
{
    public static IEnumerable<object[]> AllMessages() => new[]
    {
        Messages.SmsHelp, Messages.SmsSealed("7Q2K"), Messages.SmsStatusSealed("7Q2K"), Messages.SmsStatusOpen("7Q2K"),
        Messages.SmsCaseOpened("7Q2K"), Messages.UssdAskFactory, Messages.UssdScreen1("4821"), Messages.UssdScreen2,
        Messages.UssdThanks, Messages.UssdSealed("7Q2K"), Messages.InvalidPrefix + Messages.UssdScreen2,
        Messages.TryAgainLater, Messages.RemindersOn, Messages.RemindersPending, Messages.RemindersOff,
        Messages.RemindersTryAgain, Messages.MonthlyReminder,
    }.Select(m => new object[] { m });

    [Fact]
    public void EveryFixedTextIsInTheListAbove()
    {
        var listed = AllMessages().Select(m => (string)m[0]).ToHashSet();
        var constants = typeof(Messages).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string) && f.Name != nameof(Messages.InvalidPrefix))
            .Select(f => (Name: f.Name, Text: (string)f.GetRawConstantValue()!));
        Assert.All(constants, c => Assert.True(listed.Contains(c.Text), $"Messages.{c.Name} is not checked"));
    }

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void MessagesAreAsciiAndUnder160(string message)
    {
        Assert.True(message.Length < 160, $"Too long ({message.Length}): {message}");
        Assert.True(Encoding.UTF8.GetByteCount(message) == message.Length, $"Non-ASCII: {message}");
    }
}
