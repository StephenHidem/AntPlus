using SmallEarthTech.AntRadioInterface;
using Xunit;

namespace AntPlus.UnitTests.AntRadioInterface;

public class ChannelIdTests
{
    [Fact]
    public void Constructor_DecodesCompositeIdentifierFields()
    {
        var channel = new ChannelId(0xA6BD5678);

        Assert.Equal(0xA6BD5678u, channel.Id);
        Assert.Equal((byte)0x3D, channel.DeviceType);
        Assert.Equal(0xA5678u, channel.DeviceNumber);
        Assert.Equal(ChannelSharing.SharedChannelOneByteAddress, channel.TransmissionType);
        Assert.True(channel.IsPairingBitSet);
        Assert.True(channel.AreGlobalDataPagesUsed);
    }
}