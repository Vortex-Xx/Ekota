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
        Messages.TryAgainLater,
    }.Select(m => new object[] { m });

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void MessagesAreAsciiAndUnder160(string message)
    {
        Assert.True(message.Length < 160, $"Too long ({message.Length}): {message}");
        Assert.True(Encoding.UTF8.GetByteCount(message) == message.Length, $"Non-ASCII: {message}");
    }
}
