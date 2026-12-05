#nullable enable

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmallEarthTech.AntPlus;
using SmallEarthTech.AntPlus.DeviceProfiles;
using SmallEarthTech.AntRadioInterface;
using System.Reflection;
using Xunit;

namespace AntPlus.UnitTests;

public sealed class CoreLayerTests
{
    [Fact]
    public async Task RequestDataPage_ValidPage_SendsExactRequestAndReturnsRadioStatus()
    {
        var channelId = new ChannelId(0x00123456);
        const int timeout = 60_000;
        var channel = new Mock<IAntChannel>();
        var device = new Mock<AntDevice>(MockBehavior.Loose, channelId, channel.Object, NullLogger<AntDevice>.Instance, timeout);
        byte[] expectedMessage = [0x46, 0x34, 0x12, 0x12, 0x34, 3, 3, 1];
        channel.Setup(item => item.SendExtAcknowledgedDataAsync(channelId,
                It.Is<byte[]>(message => message.SequenceEqual(expectedMessage)), (uint)timeout))
            .ReturnsAsync(MessagingReturnCode.Timeout);

        var result = await device.Object.RequestDataPage(HeartRate.DataPage.ProductInfo,
            descriptor1: 0x12, descriptor2: 0x34, transmissionResponse: 3, slaveSerialNumber: 0x1234);

        Assert.Equal(MessagingReturnCode.Timeout, result);
        channel.Verify(item => item.SendExtAcknowledgedDataAsync(channelId,
            It.Is<byte[]>(message => message.SequenceEqual(expectedMessage)), (uint)timeout), Times.Once);
        device.Object.Dispose();
    }

    [Fact]
    public async Task RequestDataPage_UndefinedPage_ThrowsWithoutSending()
    {
        var channel = new Mock<IAntChannel>();
        var device = new Mock<AntDevice>(MockBehavior.Loose, new ChannelId(0x00010001), channel.Object,
            NullLogger<AntDevice>.Instance, 60_000);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            device.Object.RequestDataPage((HeartRate.DataPage)255));

        Assert.Equal("page", exception.ParamName);
        channel.Verify(item => item.SendExtAcknowledgedDataAsync(
            It.IsAny<ChannelId>(), It.IsAny<byte[]>(), It.IsAny<uint>()), Times.Never);
        device.Object.Dispose();
    }

    [Fact]
    public void TimeoutCallback_InvokedDeterministically_SetsOfflineAndRaisesEvent()
    {
        var device = new Mock<AntDevice>(MockBehavior.Loose, new ChannelId(0x00010001), Mock.Of<IAntChannel>(),
            NullLogger<AntDevice>.Instance, 60_000);
        object? eventSender = null;
        int eventCount = 0;
        device.Object.DeviceWentOffline += (sender, _) =>
        {
            eventSender = sender;
            eventCount++;
        };

        var callback = typeof(AntDevice).GetMethod("TimeoutCallback", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(callback);
        callback.Invoke(device.Object, [null]);

        Assert.True(device.Object.Offline);
        Assert.Same(device.Object, eventSender);
        Assert.Equal(1, eventCount);
        device.Object.Dispose();
    }

    [Fact]
    public async Task UnknownDeviceBroadcast_UpdatesMatchingPageAndOfflineCallbackRemovesDevice()
    {
        var radio = new Mock<IAntRadio>();
        var scanChannel = new Mock<IAntChannel>();
        var sendChannel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([scanChannel.Object, sendChannel.Object]);
        using var collection = new AntDeviceCollection(radio.Object, NullLoggerFactory.Instance, antDeviceTimeout: -1);
        await collection.StartScanning();
        var channelId = new ChannelId((uint)(0x55 << 16) | 0x1234);
        byte[] firstPage = [0x31, 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70];
        byte[] updatedPage = [0x31, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77];

        scanChannel.Raise(channel => channel.ChannelResponse += null, scanChannel.Object,
            new TestResponse(MessageId.BroadcastData, channelId, firstPage));
        var device = Assert.IsType<UnknownDevice>(Assert.Single(collection));
        Assert.Equal(channelId.Id, device.ChannelId.Id);
        Assert.Equal(firstPage, Assert.Single(device.DataPages));

        scanChannel.Raise(channel => channel.ChannelResponse += null, scanChannel.Object,
            new TestResponse(MessageId.BroadcastData, channelId, updatedPage));
        Assert.Same(device, Assert.Single(collection));
        Assert.Equal(updatedPage, Assert.Single(device.DataPages));

        var callback = typeof(AntDevice).GetMethod("TimeoutCallback", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(callback);
        callback.Invoke(device, [null]);
        Assert.True(device.Offline);
        Assert.Empty(collection);
    }

    [Fact]
    public async Task SendMessageChannel_TimeoutThenPass_ResetsChannelOnlyForTimeoutAndForwardsExactArguments()
    {
        var channelId = new ChannelId(0x00123456);
        byte[] data = [0x49, 1, 2, 3, 4, 5, 6, 7];
        const uint ackWaitTime = 731;
        var channel = new Mock<IAntChannel>();
        channel.SetupSequence(item => item.SendExtAcknowledgedDataAsync(channelId, data, ackWaitTime))
            .ReturnsAsync(MessagingReturnCode.Timeout)
            .ReturnsAsync(MessagingReturnCode.Pass);
        channel.Setup(item => item.UnassignChannel(ackWaitTime)).Returns(true);
        channel.Setup(item => item.AssignChannel(ChannelType.BaseSlaveReceive, 0, ackWaitTime)).Returns(true);
        Type implementation = typeof(AntDeviceCollection).GetNestedType("SendMessageChannel", BindingFlags.NonPublic)!;
        object coordinator = Activator.CreateInstance(implementation, new[] { channel.Object },
            Mock.Of<ILogger<AntDeviceCollection>>())!;
        var send = implementation.GetMethod("SendExtAcknowledgedDataAsync");
        Assert.NotNull(send);

        var first = await (Task<MessagingReturnCode>)send.Invoke(coordinator, [channelId, data, ackWaitTime])!;
        var second = await (Task<MessagingReturnCode>)send.Invoke(coordinator, [channelId, data, ackWaitTime])!;

        Assert.Equal(MessagingReturnCode.Timeout, first);
        Assert.Equal(MessagingReturnCode.Pass, second);
        channel.Verify(item => item.SendExtAcknowledgedDataAsync(channelId, data, ackWaitTime), Times.Exactly(2));
        channel.Verify(item => item.UnassignChannel(ackWaitTime), Times.Once);
        channel.Verify(item => item.AssignChannel(ChannelType.BaseSlaveReceive, 0, ackWaitTime), Times.Once);
    }

    private sealed class TestResponse : AntResponse
    {
        public TestResponse(MessageId id, ChannelId channelId, byte[] payload)
        {
            ResponseId = id;
            ChannelId = channelId;
            Payload = payload;
        }
    }
}