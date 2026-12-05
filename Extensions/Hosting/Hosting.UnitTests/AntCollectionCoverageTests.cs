using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SmallEarthTech.AntPlus;
using SmallEarthTech.AntPlus.DeviceProfiles;
using SmallEarthTech.AntPlus.Extensions.Hosting;
using SmallEarthTech.AntRadioInterface;
using System.IO;
using System.Reflection;

namespace Hosting.UnitTests;

[Collection("Shared host service collection")]
public sealed class AntCollectionCoverageTests
{
    private readonly Mock<ILogger<AntCollection>> _logger = new();
    private readonly TimeoutOptions _timeout = new() { Timeout = -1, MissedMessages = null };

    [Fact]
    public async Task MessageHandler_IgnoresMalformedAndUnsupportedResponses()
    {
        var radio = new Mock<IAntRadio>();
        var channel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([channel.Object]);
        using var collection = new AntCollection(Mock.Of<IServiceProvider>(), radio.Object, _logger.Object,
            Options.Create(_timeout));
        await collection.StartScanning();

        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.BroadcastData, new ChannelId(1), null));
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.BroadcastData, new ChannelId(1), [1, 2]));
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.ChannelEventOrResponse, null, [0, 1]));
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse((MessageId)0x01, new ChannelId(1), [1, 2, 3]));
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.BroadcastData, null, new byte[8]));
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.ExtBroadcastData, new ChannelId(1), new byte[7]));

        Assert.Empty(collection);
    }

    [Fact]
    public async Task MessageHandler_ReopensOnlyClosedChannelZero()
    {
        var radio = new Mock<IAntRadio>();
        var control = radio.As<IAntControl>();
        control.Setup(item => item.OpenRxScanMode(It.IsAny<uint>())).Returns(true);
        var channel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([channel.Object]);
        using var collection = new AntCollection(Mock.Of<IServiceProvider>(), radio.Object, _logger.Object,
            Options.Create(_timeout));
        await collection.StartScanning();

        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.ChannelEventOrResponse, null, [1, 1, (byte)EventMsgId.ChannelClosed]));
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.ChannelEventOrResponse, null, [0, 0, (byte)EventMsgId.ChannelClosed]));
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.ChannelEventOrResponse, null, [0, 1, (byte)EventMsgId.RxFailed]));
        control.Verify(item => item.OpenRxScanMode(It.IsAny<uint>()), Times.Never);

        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.ChannelEventOrResponse, null, [0, 1, (byte)EventMsgId.ChannelClosed]));

        control.Verify(item => item.OpenRxScanMode(It.IsAny<uint>()), Times.Once);
        Assert.Empty(collection);
    }

    [Fact]
    public async Task MessageHandler_LogsWhenRadioCannotReopenClosedChannel()
    {
        var radio = new Mock<IAntRadio>();
        var channel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([channel.Object]);
        using var collection = new AntCollection(Mock.Of<IServiceProvider>(), radio.Object, _logger.Object,
            Options.Create(_timeout));
        await collection.StartScanning();

        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.ChannelEventOrResponse, null, [0, 1, (byte)EventMsgId.ChannelClosed]));

        _logger.Verify(logger => logger.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        Assert.Empty(collection);
    }

    [Fact]
    public async Task MessageHandler_UsesSelectorAndDispatchesToTheSameDevice()
    {
        const byte deviceType = 42;
        var services = new ServiceCollection();
        services.AddLogging();
        var selector = new Mock<ISelectImplementation>();
        selector.Setup(item => item.SelectImplementationType(It.IsAny<byte[]>())).Returns(typeof(TestAntDevice));
        services.AddKeyedSingleton<ISelectImplementation>(deviceType, selector.Object);
        using var provider = services.BuildServiceProvider();
        var radio = new Mock<IAntRadio>();
        var channel = new Mock<IAntChannel>();
        var sendChannel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([channel.Object, sendChannel.Object]);
        using var collection = new AntCollection(provider, radio.Object, _logger.Object, Options.Create(_timeout));
        await collection.StartScanning();
        var channelId = new ChannelId((uint)(deviceType << 16) | 7);
        byte[] firstPayload = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[] nextPayload = [8, 7, 6, 5, 4, 3, 2, 1];

        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.BroadcastData, channelId, firstPayload));
        var device = Assert.IsType<TestAntDevice>(Assert.Single(collection));
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.ExtBroadcastData, channelId, nextPayload));

        Assert.Same(device, Assert.Single(collection));
        Assert.Equal(2, device.ReceivedPages.Count);
        Assert.Equal(nextPayload, device.ReceivedPages[1]);
        selector.Verify(item => item.SelectImplementationType(firstPayload), Times.Once);
    }

    [Fact]
    public async Task MessageHandler_UsesUnknownDeviceWhenSelectorReturnsNull()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKeyedSingleton<ISelectImplementation>((byte)43, new TestSelector(null));
        using var provider = services.BuildServiceProvider();
        var radio = new Mock<IAntRadio>();
        var channel = new Mock<IAntChannel>();
        var sendChannel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([channel.Object, sendChannel.Object]);
        using var collection = new AntCollection(provider, radio.Object, _logger.Object, Options.Create(_timeout));
        await collection.StartScanning();
        var payload = new byte[] { 9, 8, 7, 6, 5, 4, 3, 2 };

        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.BroadcastData, new ChannelId((uint)(43 << 16) | 4), payload));

        var unknown = Assert.IsType<UnknownDevice>(Assert.Single(collection));
        Assert.Equal(payload, Assert.Single(unknown.DataPages));
    }

    [Fact]
    public void Remove_ReturnsFalseWhenDeviceIsNotInCollection()
    {
        using var collection = new AntCollection(Mock.Of<IServiceProvider>(), Mock.Of<IAntRadio>(), _logger.Object,
            Options.Create(_timeout));
        var device = new TestAntDevice(new ChannelId(1), Mock.Of<IAntChannel>(),
            Mock.Of<ILogger<TestAntDevice>>(), _timeout);

        Assert.False(collection.Remove(device));
        Assert.Empty(collection);
        device.Dispose();
    }
    [Fact]
    public async Task MessageHandler_UsesRegisteredTypeOrUnknownDeviceWithoutSelector()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAntPlusServices();
        services.AddKeyedTransient<AntDevice, TestAntDevice>((byte)99);
        using var provider = services.BuildServiceProvider();
        var radio = new Mock<IAntRadio>();
        var channel = new Mock<IAntChannel>();
        var sendChannel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([channel.Object, sendChannel.Object]);
        using var collection = new AntCollection(provider, radio.Object, _logger.Object, Options.Create(_timeout));
        await collection.StartScanning();

        var registeredId = new ChannelId((uint)(99 << 16) | 1);
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.BroadcastData, registeredId, new byte[8]));
        var unknownId = new ChannelId((uint)(100 << 16) | 2);
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.BroadcastData, unknownId, [4, 3, 2, 1, 0, 0, 0, 0]));

        Assert.Collection(collection,
            device => Assert.IsType<TestAntDevice>(device),
            device => Assert.IsType<UnknownDevice>(device));
        Assert.Single(Assert.IsType<TestAntDevice>(collection[0]).ReceivedPages);
        Assert.Equal((byte)4, Assert.IsType<UnknownDevice>(collection[1]).DataPages.Single()[0]);
    }

    [Fact]
    public async Task DeviceWentOffline_RemovesDeviceAndDisposeClearsCollection()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKeyedSingleton<ISelectImplementation>((byte)42, new TestSelector(typeof(TestAntDevice)));
        using var provider = services.BuildServiceProvider();
        var radio = new Mock<IAntRadio>();
        var channel = new Mock<IAntChannel>();
        var sendChannel = new Mock<IAntChannel>();
        radio.Setup(item => item.InitializeContinuousScanMode()).ReturnsAsync([channel.Object, sendChannel.Object]);
        var collection = new AntCollection(provider, radio.Object, _logger.Object, Options.Create(_timeout));
        await collection.StartScanning();
        var channelId = new ChannelId((uint)(42 << 16) | 3);
        channel.Raise(item => item.ChannelResponse += null, channel.Object,
            new TestResponse(MessageId.BroadcastData, channelId, new byte[8]));
        var device = Assert.IsType<TestAntDevice>(Assert.Single(collection));

        typeof(AntDevice).GetMethod("TimeoutCallback", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(device, [null]);

        Assert.Empty(collection);
        collection.Add(device);
        collection.Dispose();
        Assert.Empty(collection);
        channel.Verify(item => item.Dispose(), Times.Once);
    }

    [Fact]
    public void Dispose_WithoutInitializedChannelsIsSafe()
    {
        using var collection = new AntCollection(Mock.Of<IServiceProvider>(), Mock.Of<IAntRadio>(), _logger.Object,
            Options.Create(_timeout));
        var device = new TestAntDevice(new ChannelId(1), Mock.Of<IAntChannel>(),
            Mock.Of<ILogger<TestAntDevice>>(), _timeout);
        collection.Add(device);

        collection.Dispose();

        Assert.Empty(collection);
    }

    public sealed class TestAntDevice : AntDevice
    {
        public override int ChannelCount => 8192;
        public override Stream? DeviceImageStream => null;
        public List<byte[]> ReceivedPages { get; } = [];

        public TestAntDevice(ChannelId channelId, IAntChannel channel, ILogger<TestAntDevice> logger,
            TimeoutOptions? options) : base(channelId, channel, logger, options)
        {
        }

        public override void Parse(byte[] dataPage)
        {
            base.Parse(dataPage);
            ReceivedPages.Add(dataPage);
        }
    }

    private sealed class TestSelector(Type? selectedType) : ISelectImplementation
    {
        public Type? SelectImplementationType(byte[] page) => selectedType;
    }

    private sealed class TestResponse : AntResponse
    {
        public TestResponse(MessageId responseId, ChannelId? channelId, byte[]? payload)
        {
            ResponseId = responseId;
            ChannelId = channelId;
            Payload = payload;
        }
    }
}
[CollectionDefinition("Shared host service collection", DisableParallelization = true)]
public sealed class SharedHostServiceCollectionDefinition
{
}
