using SmallEarthTech.AntRadioInterface;
using Xunit;

namespace AntPlus.UnitTests.AntRadioInterface;

public class AntResponseTests
{
    [Fact]
    public void FlagByte_ValuesComposeToTheExtendedMessageFlags()
    {
        FlagByte flags = FlagByte.RxTimestamp | FlagByte.Rssi | FlagByte.ChannelId;

        Assert.Equal((FlagByte)0xE0, flags);
        Assert.True(flags.HasFlag(FlagByte.RxTimestamp));
        Assert.True(flags.HasFlag(FlagByte.Rssi));
        Assert.True(flags.HasFlag(FlagByte.ChannelId));
        Assert.False(flags.HasFlag((FlagByte)0x10));
    }

    [Fact]
    public void MessageId_UsesProtocolByteValuesForDataAndRadioResponses()
    {
        Assert.Equal((MessageId)0x4E, MessageId.BroadcastData);
        Assert.Equal((MessageId)0x54, MessageId.RadioCapabilities);
        Assert.Equal((MessageId)0x6F, MessageId.StartupMessage);
    }
}